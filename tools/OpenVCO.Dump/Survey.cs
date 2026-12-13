using System.Diagnostics;
using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Effects;
using OpenVCO.Formats.Shaders;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Misc;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;
using OpenVCO.Formats.Textures;
using OpenVCO.Formats.Ui;

namespace OpenVCO.Dump;

/// <summary>Parses every resource file of each known format and reports statistics and failures.</summary>
public sealed class Survey(ResourceLocator locator, Dictionary<string, string> options)
{
    private readonly int _maxFailures = int.Parse(options.GetValueOrDefault("failures") ?? "15");
    private int _totalFailures;

    private sealed class Category(string name)
    {
        public string Name { get; } = name;
        public int Files;
        public readonly List<string> Failures = [];
        public readonly SortedDictionary<string, int> Stats = new(StringComparer.Ordinal);
        public void Count(string key, int by = 1) => Stats[key] = Stats.GetValueOrDefault(key) + by;
    }

    public int Run()
    {
        string? only = options.GetValueOrDefault("only")?.ToLowerInvariant();
        string root = locator.ResourceRoot;
        var all = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToList();
        Console.WriteLine($"resource root: {root} ({all.Count} files)");
        IEnumerable<string> Ext(string ext) => all.Where(f => f.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
        var categories = new List<Category>();
        void Do(string key, Func<Category> action)
        {
            if (only != null && only != key) return;
            var watch = Stopwatch.StartNew();
            var category = action();
            categories.Add(category);
            Report(category, watch.Elapsed);
        }

        Do("tx", () => Each("TX textures", Ext(".tx"), (c, file) =>
        {
            var tx = TxTexture.Load(file);
            c.Count("format " + tx.Format);
            c.Count(tx.IsCubeMap ? $"cube map (flags 0x{tx.Flags:X}, {tx.FaceCount} faces x {tx.LevelCount} levels)" : "2D");
            if (tx.Flags != 0 && !tx.IsCubeMap) c.Count($"flags 0x{tx.Flags:X}");
            if (tx.IsStormCubeLayout) c.Count("cube map in the engine's own face order (+Z,+X,-Z,-X,+Y,-Y)");
            if (tx.HasPalette) c.Count("palette");
            if (!IsPow2(tx.Width) || !IsPow2(tx.Height)) c.Count("non-power-of-two");
            if (tx.FirstLevelSize != TxFormatInfo.LevelSize(tx.Format, tx.Width, tx.Height)) c.Count("first-level size field mismatch");
            if (options.ContainsKey("decode")) tx.DecodeRgba32();
        }));

        Do("gm", () => Each("GM models", Ext(".gm"), (c, file) =>
        {
            var gm = GmModel.Load(file);
            foreach (var b in gm.Buffers) c.Count($"vertex type {b.Type} (stride {b.Stride})");
            c.Count($"header flags 0x{gm.Flags:X}");
            if (gm.Lights.Length > 0) c.Count("files with lights");
            if (gm.Labels.Length > 0) c.Count("files with labels");
            if (gm.Collision != null) c.Count("files with collision block");
            if (gm.IsSkinned) c.Count("skinned files");
            c.Count("objects", gm.Objects.Length);
            c.Count("triangles", gm.TriangleCount);
            foreach (var o in gm.Objects)
            {
                if (o.MaterialIndex < 0 || o.MaterialIndex >= gm.Materials.Length) c.Count("object material out of range");
                c.Count($"object flags 0x{o.Flags:X}");
                if (!o.IsVisible && o.IsCollidable) c.Count("objects: invisible collision (no 0x1, 0x10)");
            }
            foreach (var l in gm.Lights) c.Count($"light type {l.Type}, flags {l.Flags}");
            foreach (var m in gm.Materials)
                for (int i = 0; i < 4; i++)
                {
                    if (m.LayerKinds[i] != 0) c.Count($"material layer kind {m.LayerKinds[i]}");
                    if (m.LayerKinds[i] != 0 && (m.LayerTextures[i] < 0 || m.LayerTextures[i] >= gm.Textures.Length)) c.Count("material texture out of range");
                }
            if (gm.Collision != null)
            {
                var col = gm.Collision;
                if (col.FaceCount != gm.TriangleCount) c.Count("collision faces != triangles");
                if (col.FaceCount != gm.CollisionTriangleCount) throw new FormatException("collision faces != triangles of the 0x10 objects");
                int running = 0;
                foreach (var o in gm.CollisionObjects)
                {
                    running += o.TriangleCount;
                    if (o.ATriangles != running) throw new FormatException("object +0x64 is not the running collision triangle total");
                }
                int vectors = col.Vectors.Length;
                if (col.FaceIndices.Any(i => i >= vectors)) c.Count("collision face index out of range");
                // walk the tree from the root: children ahead of their parent and in range, face ids in range
                var covered = new bool[col.FaceCount];
                var stack = new Stack<int>();
                var seen = new HashSet<int>();
                stack.Push(0);
                while (stack.Count > 0)
                {
                    int i = stack.Pop();
                    if (!seen.Add(i)) throw new FormatException($"collision node {i} reached twice");
                    var node = col.Node(i);
                    foreach (int f in col.NodeFaces(i))
                        if (f < 0 || f >= col.FaceCount) throw new FormatException($"collision node {i} face {f} out of range");
                        else covered[f] = true;
                    foreach (int child in new[] { node.Left, node.Right })
                        if (child >= 0)
                        {
                            if (child <= i || child >= col.NodeCount) throw new FormatException($"collision node {i} child {child} out of range");
                            stack.Push(child);
                        }
                }
                c.Count("collision tree nodes reachable", seen.Count);
                c.Count("collision node records", col.NodeCount);
                if (covered.Any(x => !x)) c.Count("collision files with faces outside the tree");
            }
            Winding(c, gm);
            CheckBounds(c, gm);
        }));

        Do("bon", () => Each("BON skeletons", Ext(".bon"), (c, file) =>
        {
            var bon = BonFile.Load(file);
            c.Count($"bones {Bucket(bon.BoneCount)}");
        }));

        Do("an", () => Each("AN animations", Ext(".an"), (c, file) =>
        {
            var an = AnFile.Load(file);
            c.Count($"fps {an.FramesPerSecond}");
            c.Count(an.StartPositions != null ? "embedded start positions" : "needs .BON");
            c.Count("frames", an.FrameCount);
            foreach (var bone in an.Rotations)
                foreach (var q in bone)
                    if (Math.Abs(q.Length() - 1) > 0.01f) { c.Count("non-unit quaternion"); return; }
        }));

        Do("ani", () => Each("ANI clip lists", Ext(".ani"), (c, file) =>
        {
            var ani = AniFile.Load(file);
            c.Count("clips", ani.Clips.Count);
            string? anPath = locator.Find("animation/" + ani.AnimationFile);
            if (anPath == null) { c.Count("referenced .an missing (" + ani.AnimationFile + ")"); return; }
            var an = AnFile.Load(anPath);
            foreach (var clip in ani.Clips)
            {
                if (clip.EndFrame >= an.FrameCount || clip.StartFrame > clip.EndFrame) c.Count("clip range outside .an");
                c.Count("type " + clip.Playback);
                if (clip.Speed != 1f) c.Count("clips with speed != 1");
                if (clip.LoopSpecified) c.Count(clip.Loop ? "loop = true" : "loop = false");
            }
        }));

        Do("skeleton", () => Each("object skeleton pairs (ini/objects BONE+ANIMATION)", Ext(".ini").Where(f => f.Replace('\\', '/').Contains("/ini/objects/", StringComparison.OrdinalIgnoreCase)), (c, file) =>
        {
            var definition = ObjectDefinition.Load(file);
            foreach (var part in definition.Parts)
            {
                if (part.Animation == null) continue;
                c.Count("parts with animation");
                string? aniPath = locator.Find($"animation/{part.Animation}.ani");
                if (aniPath == null) { c.Count("ani missing"); continue; }
                var ani = AniFile.Load(aniPath);
                string? anPath = locator.Find("animation/" + ani.AnimationFile);
                if (anPath == null) { c.Count("an missing"); continue; }
                var an = AnFile.Load(anPath);
                if (part.Bone == null) { c.Count(an.StartPositions != null ? "no BONE, AN has start positions" : "no BONE"); continue; }
                string? bonPath = locator.Find($"animation/{part.Bone}.BON");
                if (bonPath == null) { c.Count("BON missing"); continue; }
                var bon = BonFile.Load(bonPath);
                c.Count(bon.BoneCount == an.BoneCount ? "BON/AN bone counts match" : "BON/AN bone count MISMATCH");
            }
        }));

        Do("ini", () => Each("INI files (generic parse)", Ext(".ini"), (c, file) =>
        {
            var ini = IniFile.Load(file);
            c.Count("sections", ini.Sections.Count - 1);
            if (ini.Sections.Count == 1 && ini.Global.Entries.Count == 0) c.Count("empty");
        }));

        Do("scene", () => Each("scene INIs", Ext(".ini").Where(f => f.Replace('\\', '/').Contains("/ini/scenes/", StringComparison.OrdinalIgnoreCase)), (c, file) =>
        {
            var scene = SceneDefinition.Load(file);
            c.Count(scene.IsSea ? "sea" : scene.IsCity ? "city" : scene.IsIsland ? "island" : "other");
            c.Count("models", scene.Models.Count);
            if (scene.WalkPatch != null) c.Count("has walk patch");
            foreach (var model in scene.Models)
            {
                if (locator.FindModel(model.ModelFile) != null) c.Count("model found at MODELPATH");
                else if (locator.FindSceneModel(model) != null) c.Count("model found in MODELPATH/day/<n>/");
                else c.Count("referenced model missing from install");
            }
        }));

        Do("ui", () =>
        {
            var lib = UiCommands.Library(locator);
            bool IsUiIni(string f)
            {
                string p = f.Replace('\\', '/');
                return (p.Contains("/ini/window/", StringComparison.OrdinalIgnoreCase) || p.Contains("/ini/window_template/", StringComparison.OrdinalIgnoreCase)
                        || p.Contains("/UI/draw/", StringComparison.OrdinalIgnoreCase) || p.EndsWith("/ini/fonts.ini", StringComparison.OrdinalIgnoreCase)
                        || p.EndsWith("/UI/ExportAttName.ini", StringComparison.OrdinalIgnoreCase))
                       && !p.EndsWith("folderinfo.dat", StringComparison.OrdinalIgnoreCase) && !p.EndsWith(".dat", StringComparison.OrdinalIgnoreCase);
            }
            var files = all.Where(f => IsUiIni(f) || f.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && f.Replace('\\', '/').Contains("/UI/", StringComparison.OrdinalIgnoreCase)
                                       || f.EndsWith(".idres", StringComparison.OrdinalIgnoreCase)).ToList();
            var category = Each("UI definitions (XML dialogs/types, window INIs, draw/control tables, fonts, idres text)", files, (c, file) =>
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext == ".xml")
                {
                    var doc = UiXmlDocument.Load(file);
                    int elements = doc.Root.Descendants().Count();
                    c.Count("xml files");
                    c.Count("xml elements", elements);
                    if (doc.Warnings.Count > 0) throw new FormatException("xml structure: " + doc.Warnings[0]);
                    if (doc.DeclaredEncoding.Length > 0) c.Count("xml declared " + doc.DeclaredEncoding.ToUpperInvariant());
                }
                else if (ext == ".idres")
                {
                    var t = new UiTextTable();
                    c.Count("idres strings", t.LoadIdres(file));
                }
                else
                {
                    var ini = IniFile.Load(file);
                    c.Count("window/draw/font ini files (" + ext + ")");
                    c.Count("ini sections", ini.Sections.Count - 1);
                }
            });
            int before = category.Failures.Count;
            // resolution over the whole library: every XML window and INI section must build
            foreach (var w in lib.XmlWindows.Values.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var e = lib.BuildXmlFile(w);
                    category.Count("xml windows built");
                    if (e != null) category.Count("xml controls built", e.Descendants().Count() + 1);
                }
                catch (Exception ex) { category.Failures.Add(w + ": build " + ex.Message); }
            }
            foreach (var t in lib.Controls.All)
            {
                try { lib.BuildIni(t.Name); category.Count("ini sections built"); }
                catch (Exception ex) { category.Failures.Add("[" + t.Name + "]: build " + ex.Message); }
            }
            foreach (string s in UiScreens.Names)
            {
                var e = lib.Open(s);
                if (e == null) category.Failures.Add("screen " + s + " failed");
                else category.Count("screens built");
            }
            foreach (var d in lib.Draws.All)
            {
                category.Count("draw " + d.Kind);
                if (d.Kind == UiDrawKind.Texture)
                {
                    if (lib.TexturePath(d) == null) category.Count("draw texture missing from install (" + (d.Texture ?? "-").ToLowerInvariant() + ")");
                    else category.Count("draw texture found");
                }
            }
            category.Count("unresolved references while building (distinct)", lib.Warnings.Distinct().Count());
            foreach (var group in lib.Warnings.Distinct().GroupBy(w => w.Split(' ')[0] + " " + (w.Contains("not found") ? "not found" : "")))
                category.Count("  unresolved " + group.Key, group.Count());
            foreach (string w in lib.Warnings.Distinct()) category.Count("  ref: " + w);
            category.Count("display strings loaded (en)", lib.Text.Count);
            category.Count("fonts", lib.Fonts.All.Count());
            _totalFailures += category.Failures.Count - before;
            return category;
        });

        Do("col", () => Each("COL vertex light files", Ext(".col"), (c, file) =>
        {
            var colors = ColFile.Load(file);
            if (!ColFile.IsWholeSize(new FileInfo(file).Length)) c.Count("damaged: size not a multiple of 4 (read leniently)");
            string name = Path.GetFileNameWithoutExtension(file);
            int underscore = name.LastIndexOf('_');
            string baseName = underscore > 0 ? name[..underscore] : name;
            string folder = Path.GetDirectoryName(file)!;
            string? gm = Directory.EnumerateFiles(folder).FirstOrDefault(f => string.Equals(Path.GetFileNameWithoutExtension(f), baseName, StringComparison.OrdinalIgnoreCase) && f.EndsWith(".gm", StringComparison.OrdinalIgnoreCase));
            if (gm == null)
            {
                string parent = Path.GetDirectoryName(folder)!;
                gm = Directory.EnumerateFiles(Path.GetDirectoryName(parent)!).FirstOrDefault(f => string.Equals(Path.GetFileNameWithoutExtension(f), baseName, StringComparison.OrdinalIgnoreCase) && f.EndsWith(".gm", StringComparison.OrdinalIgnoreCase));
            }
            if (gm == null) { c.Count("no GM beside it"); return; }
            int vertices = GmModel.Load(gm).VertexCount;
            if (vertices == colors.Length) c.Count("count == GM vertex count");
            else
            {
                c.Count("ignored by the engine rule (count != vertex count: the whole file is skipped)");
                c.Count("stale (count differs from GM; client data inconsistency, not a parse error)");
                if (c.Stats.GetValueOrDefault("stale (count differs from GM; client data inconsistency, not a parse error)") <= 3)
                    Console.WriteLine($"   note: {Path.GetRelativePath(locator.ResourceRoot, file)} has {colors.Length} colours vs {vertices} vertices");
            }
        }));

        string techniques = Path.Combine(Path.GetDirectoryName(root.TrimEnd('\\', '/'))!, "DLL", "Techniques");
        IEnumerable<string> shaFiles = Directory.Exists(techniques) ? Directory.EnumerateFiles(techniques, "*.sha", SearchOption.AllDirectories) : [];
        Do("sha", () => Each(".sha technique files (DLL/Techniques)", shaFiles, (c, file) =>
        {
            var sha = ShaFile.Load(file);
            if (sha.Warnings.Count > 0) throw new FormatException("sha: " + sha.Warnings[0]);
            c.Count("blocks", sha.Blocks.Count);
            c.Count("shader programs", sha.Programs.Count);
            foreach (var block in sha.Blocks)
            {
                if (block.FirstPass == null) c.Count("blocks without a pass");
                else if (!block.FirstPass.States.Draws) c.Count("blocks whose first pass has no Render.Draw");
                c.Count("techniques", block.Techniques.Count);
            }
        }));

        Do("effects", () => Each("effect INIs (particles, lights, blade)", Ext(".ini").Where(f =>
        {
            string n = Path.GetFileName(f).ToLowerInvariant();
            return n == "particles.ini" || n == "lights.ini" || n == "blade.ini";
        }), (c, file) =>
        {
            switch (Path.GetFileName(file).ToLowerInvariant())
            {
                case "particles.ini":
                    var particles = ParticlesIni.Load(file);
                    c.Count("particle systems", particles.Systems.Count);
                    c.Count("particle systems with key_pspeed", particles.Systems.Values.Count(s => !s.SpeedCurve.IsEmpty));
                    c.Count("particle systems with weight x gravity", particles.Systems.Values.Count(s => s.SinkPerMillisecond != 0));
                    break;
                case "lights.ini":
                    var lights = LightsIni.Load(file);
                    c.Count("lamp types", lights.Types.Count);
                    c.Count("lamp types with corona", lights.Types.Values.Count(t => t.HasCorona));
                    break;
                default:
                    var blade = BladeIni.Load(file);
                    c.Count("blade styles", blade.Styles.Count);
                    c.Count("blade styles with life time", blade.Styles.Values.Count(s => s.LifeTime != null));
                    break;
            }
        }));

        Do("path", () => Each("PATH grids", Ext(".path"), (c, file) =>
        {
            var grid = PathGrid.Load(file);
            c.Count($"{grid.Columns}x{grid.Rows}");
        }));

        Do("grs", () => Each("GRS grass (header only)", Ext(".grs"), (c, file) =>
        {
            var grass = GrassFile.Load(file);
            c.Count("cells", grass.Columns * grass.Rows);
        }));

        Do("other", () => Each("DRM / TSX (magic only)", Ext(".drm").Concat(Ext(".tsx")), (c, file) =>
        {
            var head = new byte[8];
            using (var stream = File.OpenRead(file)) stream.ReadExactly(head, 0, Math.Min(8, (int)stream.Length));
            c.Count(Path.GetExtension(file).ToLowerInvariant() + " magic '" + System.Text.Encoding.ASCII.GetString(head, 0, 4).Replace("\0", ".") + "'");
        }));

        Do("folderinfo", () => Each("folderinfo.dat manifests", all.Where(f => Path.GetFileName(f).Equals("folderinfo.dat", StringComparison.OrdinalIgnoreCase)), (c, file) =>
        {
            var info = FolderInfo.Load(file);
            c.Count("entries", info.Entries.Count);
            string folder = Path.GetDirectoryName(file)!;
            foreach (var entry in info.Entries)
            {
                string target = Path.Combine(folder, entry.Name);
                if (!File.Exists(target)) c.Count("listed file missing");
                else if (new FileInfo(target).Length != entry.Size) c.Count("size differs from disk");
            }
        }));

        Console.WriteLine();
        Console.WriteLine("SUMMARY");
        foreach (var category in categories)
            Console.WriteLine($"  {category.Name,-50} {category.Files,6} files  {category.Failures.Count,4} failures");
        return _totalFailures == 0 ? 0 : 3;
    }

    private Category Each(string name, IEnumerable<string> files, Action<Category, string> action)
    {
        var category = new Category(name);
        foreach (string file in files)
        {
            category.Files++;
            try { action(category, file); }
            catch (Exception e) when (e is FormatException or IOException or ArgumentException or IndexOutOfRangeException or OverflowException)
            {
                category.Failures.Add(Path.GetRelativePath(locator.ResourceRoot, file) + ": " + e.Message);
            }
        }
        _totalFailures += category.Failures.Count;
        return category;
    }

    private void Report(Category category, TimeSpan elapsed)
    {
        Console.WriteLine();
        Console.WriteLine($"== {category.Name}: {category.Files} files, {category.Failures.Count} failures ({elapsed.TotalSeconds:F1}s)");
        foreach (var (key, value) in category.Stats) Console.WriteLine($"   {key}: {value}");
        foreach (string failure in category.Failures.Take(_maxFailures)) Console.WriteLine("   FAIL " + failure);
        if (category.Failures.Count > _maxFailures) Console.WriteLine($"   ... {category.Failures.Count - _maxFailures} more");
    }

    private static bool IsPow2(int v) => v > 0 && (v & (v - 1)) == 0;
    private static string Bucket(int n) => n <= 10 ? "1-10" : n <= 30 ? "11-30" : n <= 60 ? "31-60" : "61+";

    /// <summary>Compares raw D3D winding with stored normals: dot(cross(b-a, c-a), n) &gt; 0 means clockwise front faces in LH space.</summary>
    private static void Winding(Category c, GmModel gm)
    {
        int positive = 0, negative = 0;
        foreach (var obj in gm.Objects)
        {
            var buffer = gm.Buffers[obj.BufferIndex];
            foreach (var (a, b, cc) in gm.ObjectTriangles(obj))
            {
                var pa = buffer.Positions[a];
                var cross = Vector3.Cross(buffer.Positions[b] - pa, buffer.Positions[cc] - pa);
                if (cross.LengthSquared() < 1e-12f) continue;
                float dot = Vector3.Dot(cross, buffer.Normals[a] + buffer.Normals[b] + buffer.Normals[cc]);
                if (dot > 0) positive++; else if (dot < 0) negative++;
            }
        }
        c.Count("triangles cross.normal > 0 (raw)", positive);
        c.Count("triangles cross.normal < 0 (raw)", negative);
    }

    private static void CheckBounds(Category c, GmModel gm)
    {
        if (gm.VertexCount == 0) return;
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var b in gm.Buffers)
            foreach (var p in b.Positions) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
        var size = max - min;
        var center = (min + max) / 2;
        float tolerance = 1e-3f * Math.Max(1, size.Length());
        if (Vector3.Distance(size, gm.BoundsSize) <= tolerance && Vector3.Distance(center, gm.BoundsCenter) <= tolerance) c.Count("header bounds == vertex bbox");
        else c.Count("header bounds differ from vertex bbox");
    }
}
