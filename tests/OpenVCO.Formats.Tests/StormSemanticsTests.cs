using System.Numerics;
using System.Text;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Effects;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;
using OpenVCO.Formats.Shaders;
using OpenVCO.Formats.Textures;

namespace OpenVCO.Formats.Tests;

/// <summary>
/// The engine-behaviour fields and rules described in docs/formats.md ("Storm behaviour"): GM material floats, object flags,
/// collision running totals and tree, label tail, light record, .ani speed/type/loop, particles.ini units and curves,
/// .sha technique grammar, .tx palette and cube order, lights.ini flicker/corona, blade.ini, grass extents, INI key rules,
/// the COL vertex-count rule and locator facing. Client tests run over both installs.
/// </summary>
public class StormSemanticsTests
{
    // ---------- synthetic GM with every record kind and a two-face collision tree ----------

    /// <summary>A GM with one light, one label, two objects (a visible collidable quad and an invisible non-collidable
    /// triangle) and a collision block whose root node stores both faces (the second face id runs into node 1).</summary>
    public static byte[] BuildModel()
    {
        var strings = Encoding.ASCII.GetBytes("mat\0tex.tga\0quad\0tri\0firelight\0locator\0start\0");
        int sMat = 0, sTex = 4, sQuad = 12, sTri = 17, sFire = 21, sLoc = 31, sStart = 39;
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(GmModel.Magic);
        w.Write(GmModel.CollisionFlag);
        w.Write(strings.Length);
        w.Write(0);                  // names
        w.Write(1);                  // textures
        w.Write(1);                  // materials
        w.Write(1);                  // lights
        w.Write(1);                  // labels
        w.Write(2);                  // objects
        w.Write(3);                  // triangles
        w.Write(1);                  // buffers
        foreach (float f in new[] { 2f, 0f, 2f, 0f, 0f, 0f, 1.5f }) w.Write(f);
        w.Write(strings);
        w.Write(sTex);
        // material: diffuse 0.4, specular 0.6, power 10, self-illum 0
        w.Write(sMat); w.Write(sMat);
        foreach (float f in new[] { 0.4f, 0.6f, 10f, 0f }) w.Write(f);
        foreach (int k in new[] { 1, 0, 0, 0 }) w.Write(k);
        foreach (int t in new[] { 0, -1, -1, -1 }) w.Write(t);
        // light: flags 1 (shadow), type 1 (spot)
        w.Write(1); w.Write(1); w.Write(sLoc); w.Write(sFire);
        foreach (float f in new[] { 1f, 0.5f, 0.25f, 12f, 1f, 2f, 3f, 9f, 0.01f, 0.02f, 0.3f, 0.6f, 1f, 0f, -1f, 0f }) w.Write(f);
        // label "locator/start", facing +X (forward row = (1, 0, 0)), at (5, 0, 7); bones 3,4,5,6, weights .1 .2 .3 .4
        w.Write(sLoc); w.Write(sStart); w.Write(0);
        var m = new Matrix4x4(0, 0, -1, 0, 0, 1, 0, 0, 1, 0, 0, 0, 5, 0, 7, 1);
        foreach (float f in new[] { m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44 }) w.Write(f);
        w.Write(3); w.Write(4); w.Write(5); w.Write(6);
        foreach (float f in new[] { 0.1f, 0.2f, 0.3f, 0.4f }) w.Write(f);
        // object 0: quad (2 tris, vertices 0..3), flags 0xC1F, atriangles 2
        WriteObject(w, sQuad, 0xC1F, 0, 2, 0, 4, 0, 2);
        // object 1: triangle (vertices 4..6), flags 0xC0E (invisible, no collision), +0x64 garbage
        WriteObject(w, sTri, 0xC0E, 0, 1, 2, 3, 4, 12345);
        foreach (ushort i in new ushort[] { 0, 1, 2, 0, 2, 3, 0, 1, 2 }) w.Write(i);
        w.Write(0); w.Write(7 * 36);
        var positions = new[]
        {
            new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, -1),
            new Vector3(0, 1, 0), new Vector3(0, 2, 0), new Vector3(1, 1, 0),
        };
        foreach (var p in positions)
        {
            w.Write(p.X); w.Write(p.Y); w.Write(p.Z);
            w.Write(0f); w.Write(1f); w.Write(0f);
            w.Write(0xFF7F7F7Fu);
            w.Write(0f); w.Write(0f);
        }
        // collision: 2 node records (root + the bytes its second face id runs into), 4 vectors, 2 faces
        w.Write(2); w.Write(4); w.Write(2);
        // root: plane y = 0 (normal +Y, d 0), packed: child base 0, no children, 2 faces; faces 0 and 1 from +0x14
        w.Write(0f); w.Write(1f); w.Write(0f); w.Write(0f);
        w.Write(2u << 24);
        w.Write(new byte[] { 0, 0, 0, 1 });          // face 0 (3 bytes) + first byte of face 1
        w.Write(new byte[] { 0, 0 });                // rest of face 1, in node record 1
        w.Write(new byte[22]);
        for (int i = 0; i < 4; i++) { w.Write(positions[i].X); w.Write(positions[i].Y); w.Write(positions[i].Z); }
        foreach (int v in new[] { 0, 1, 2, 0, 2, 3 }) { w.Write((byte)v); w.Write((byte)0); w.Write((byte)0); }
        return stream.ToArray();
    }

    private static void WriteObject(BinaryWriter w, int name, uint flags, int buffer, int triangles, int firstTriangle, int vertices, int firstVertex, int extra)
    {
        w.Write(0); w.Write(name); w.Write(flags);
        foreach (float f in new[] { 0f, 0f, 0f, 1.5f }) w.Write(f);
        w.Write(buffer); w.Write(triangles); w.Write(firstTriangle); w.Write(vertices); w.Write(firstVertex); w.Write(0);
        w.Write(new byte[48]);
        w.Write(extra);
    }

    [Fact]
    public void GmRecordsExposeTheEngineFields()
    {
        var gm = GmModel.Read(BuildModel());
        var material = gm.Materials[0];
        Assert.Equal((0.4f, 0.6f, 10f, 0f), (material.Diffuse, material.Specular, material.Power, material.SelfIllumination));

        var light = gm.Lights[0];
        Assert.True(light.CastsShadows);
        Assert.Equal(GmLightType.Spot, light.Type);
        Assert.Equal("locator", light.Group);
        Assert.Equal("firelight", light.Name);
        Assert.Equal(new Vector3(9f, 0.01f, 0.02f), light.Attenuation);
        Assert.Equal((0.3f, 0.6f, 1f), (light.Inner, light.Outer, light.Falloff));
        Assert.Equal(new Vector3(0, -1, 0), light.Direction);
        Assert.Equal(1f / (9f + 0.01f * 2f + 0.02f * 4f), light.AttenuationAt(2f), 5);
        Assert.Equal(0f, light.AttenuationAt(13f));

        var label = gm.Labels[0];
        Assert.Equal(new[] { 3, 4, 5, 6 }, label.Bones);
        Assert.Equal(new[] { 0.1f, 0.2f, 0.3f, 0.4f }, label.Weights);
        Assert.Equal(MathF.PI / 2, label.Yaw, 4);                      // forward row (1,0,0): facing +X
        Assert.Equal(900, label.YawTenths);

        var quad = gm.Objects[0];
        var tri = gm.Objects[1];
        Assert.True(quad.IsVisible && quad.IsCollidable && quad.HasFlag(GmObjectFlags.Vco800 | GmObjectFlags.Vco400));
        Assert.False(tri.IsVisible || tri.IsCollidable);
        Assert.Equal(new[] { quad }, gm.CollisionObjects);
        Assert.Equal(2, gm.CollisionTriangleCount);
        Assert.Equal(gm.Collision!.FaceCount, gm.CollisionTriangleCount);
        Assert.Equal((quad, 1), gm.CollisionFaceOwner(1)!.Value);
        Assert.Null(gm.CollisionFaceOwner(2));
    }

    [Fact]
    public void CollisionNodeBitsAndOverflowingFaceIds()
    {
        var c = GmModel.Read(BuildModel()).Collision!;
        var root = c.Node(0);
        Assert.Equal((2, -1, -1, 0), (root.FaceCount, root.Left, root.Right, root.Type));
        Assert.Equal(new[] { 0, 1 }, c.NodeFaces(0));                       // face 1 runs into node record 1
        var packed = new GmCollisionNode(Vector3.UnitY, 0, 5u | (1u << 23) | (3u << 24) | (2u << 28) | (1u << 30));
        Assert.Equal((5, 7, 3, 1), (packed.Left, packed.Right, packed.FaceCount, packed.Type));

        // a vertical trace hits the quad half way; a trace beside it misses (2.0, as the engine returns)
        Assert.Equal(0.5f, c.Trace(new Vector3(0.5f, 1, 0.2f), new Vector3(0.5f, -1, 0.2f), out int face), 4);
        Assert.InRange(face, 0, 1);
        Assert.Equal(GmCollision.Miss, c.Trace(new Vector3(3, 1, 0), new Vector3(3, -1, 0), out face));
        Assert.Equal(-1, face);
        Assert.Equal(0f, c.HeightAt(0.2f, -0.4f, 5f, -5f)!.Value, 4);
        Assert.Single(c.FacesInSphere(new Vector3(0.9f, 0.1f, -0.5f), 0.2f));
    }

    // ---------- client data, both installs ----------

    private static IEnumerable<string> Files(string root, string extension) =>
        Directory.EnumerateFiles(Path.Combine(root, "resource"), "*" + extension, SearchOption.AllDirectories)
            .Where(f => f.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

    /// <summary>Every collision block: faces = triangles of the 0x10 objects, +0x64 is their running total, the tree walked
    /// from the root stays in range; on a sample the tree trace equals a brute-force trace over all faces.</summary>
    private static void CollisionTreesHold(string root)
    {
        int files = 0, unreachable = 0, traced = 0, hits = 0;
        var random = new Random(7);
        foreach (string path in Files(root, ".gm"))
        {
            var gm = GmModel.Load(path);
            var c = gm.Collision;
            if (c == null) continue;
            files++;
            Assert.Equal(c.FaceCount, gm.CollisionTriangleCount);
            int running = 0;
            foreach (var obj in gm.CollisionObjects)
            {
                running += obj.TriangleCount;
                Assert.Equal(running, obj.ATriangles);
            }
            var seen = new HashSet<int>();
            var covered = new bool[c.FaceCount];
            var stack = new Stack<int>();
            stack.Push(0);
            string? fault = null;
            while (stack.Count > 0 && fault == null)
            {
                int i = stack.Pop();
                if (!seen.Add(i)) { fault = $"node {i} reached twice"; break; }
                var node = c.Node(i);
                foreach (int f in c.NodeFaces(i))
                    if (f < 0 || f >= c.FaceCount) fault = $"node {i} face {f} of {c.FaceCount}";
                    else covered[f] = true;
                int left = node.Left, right = node.Right;
                if (left >= 0) { if (left <= i || left >= c.NodeCount) fault = $"node {i} left {left}"; else stack.Push(left); }
                if (right >= 0) { if (right <= i || right >= c.NodeCount) fault = $"node {i} right {right}"; else stack.Push(right); }
            }
            Assert.True(fault == null, path + ": " + fault);
            if (covered.Any(x => !x)) unreachable++;
            if (files % 40 != 1 || c.FaceCount == 0) continue;
            var min = gm.BoundsCenter - gm.BoundsSize / 2;
            var max = gm.BoundsCenter + gm.BoundsSize / 2;
            Vector3 Random3() => new(min.X + (float)random.NextDouble() * (max.X - min.X), min.Y + (float)random.NextDouble() * (max.Y - min.Y), min.Z + (float)random.NextDouble() * (max.Z - min.Z));
            for (int k = 0; k < 30; k++)
            {
                Vector3 a = Random3(), b = Random3();
                if (k % 3 == 0) { b = a; a.Y = max.Y + 5; b.Y = min.Y - 5; }
                float tree = c.Trace(a, b, out _), brute = c.TraceAllFaces(a, b, out _);
                Assert.Equal(brute, tree, 4);
                traced++;
                if (brute <= 1) hits++;
            }
        }
        Assert.True(files > 3000, $"{files} collision files");
        Assert.True(unreachable <= 2, $"{unreachable} files with faces outside the tree");   // 0.70 ship 2011064 (twice): 30 of 2800
        Assert.True(traced > 1500 && hits > traced / 5, $"{traced} traces, {hits} hits");
    }

    [Client121Fact] public void CollisionTreesHold121() => CollisionTreesHold(ClientInstall.Path121);
    [Client070Fact] public void CollisionTreesHold070() => CollisionTreesHold(ClientInstall.Path070);

    /// <summary>Scene object flags: invisible collision walls (no 0x1, with 0x10) and drawn non-colliding parts exist.</summary>
    private static (int InvisibleWalls, int DrawnNoCollision) SceneFlags(string root)
    {
        int walls = 0, drawn = 0;
        foreach (string path in Files(root, ".gm").Where(f => f.Replace('\\', '/').Contains("/scene/", StringComparison.OrdinalIgnoreCase)))
            foreach (var obj in GmModel.Load(path).Objects)
            {
                if (!obj.IsVisible && obj.IsCollidable) walls++;
                if (obj.IsVisible && !obj.IsCollidable) drawn++;
            }
        return (walls, drawn);
    }

    [Client070Fact]
    public void SceneObjectFlags070()
    {
        var (walls, drawn) = SceneFlags(ClientInstall.Path070);
        Assert.True(walls > 50, $"{walls} invisible collision objects");
        Assert.True(drawn > 500, $"{drawn} drawn objects without collision");
    }

    private static void AniKeys(string root, int reverse, int pingpong)
    {
        int rev = 0, ping = 0, speeds = 0, loops = 0;
        foreach (string path in Files(root, ".ani"))
            foreach (var clip in AniFile.Load(path).Clips)
            {
                if (clip.Playback == AnimationPlayback.Reverse) rev++;
                if (clip.Playback == AnimationPlayback.PingPong) ping++;
                if (clip.Speed != 1f) speeds++;
                if (clip.LoopSpecified) loops++;
            }
        Assert.Equal(reverse, rev);
        Assert.Equal(pingpong, ping);
        Assert.True(speeds > 500 && loops > 100, $"{speeds} clips with a speed, {loops} with loop");
    }

    [Client070Fact] public void AniSpeedTypeLoop070() => AniKeys(ClientInstall.Path070, 300, 42);

    [Fact]
    public void AniPlaybackRules()
    {
        var ini = IniFile.Parse("animation = man.an\n[a]\nstart_time = 10\nend_time = 20\nspeed = 2\ntype = reverse\nloop = false\nevent = \"x\", 50%, always\n" +
                                "[b]\nstart_time = 0\nend_time = 10\ntype=pingpong\nevent = \"y\", 3, mormal\n[c]\nstart_time = 0\nend_time = 10\n");
        var ani = AniFile.Parse(ini);
        var a = ani.Find("a")!;
        Assert.Equal((2f, AnimationPlayback.Reverse, false), (a.Speed, a.Playback, a.Loop));
        Assert.Equal(0.001f * 15 / 10 * 2, a.RatePerMillisecond(15), 6);    // 0.001 * fps / (end - start) * speed
        Assert.Equal(20f, a.FrameAt(0, 15), 3);                               // reverse starts at the end
        Assert.Equal(10f, a.FrameAt(10, 15), 3);                              // not looping: holds the start
        Assert.Equal((15, true, AnimationEventMode.Always), (a.Events[0].Frame, a.Events[0].IsPercent, a.Events[0].EventMode));
        var b = ani.Find("b")!;
        Assert.True(b.Loop);                                                  // no loop key: loops
        Assert.Equal(10f, b.FrameAt(b.PassSeconds(15), 15), 3);               // pingpong turns at the end
        Assert.Equal(5f, b.FrameAt(b.PassSeconds(15) * 1.5f, 15), 3);         // and comes back
        Assert.True(b.IsReversedAt(b.PassSeconds(15) * 1.5f, 15));
        Assert.Equal(AnimationEventMode.Normal, b.Events[0].EventMode);       // the typo "mormal" reads as normal
        Assert.True(b.Events[0].FiresWhen(false) && !b.Events[0].FiresWhen(true));
        Assert.Equal(AnimationPlayback.Normal, ani.Find("c")!.Playback);
    }

    [Fact]
    public void ParticleCurvesAndUnits()
    {
        var ini = IniFile.Parse("[p]\ntechnique = particles\nspeed = 0.01\nweight = 0.5\ngravity = 0.002\nlifetime = 1000\n" +
                                "key_pspeed = 1,100\nkey_pspeed = 0.5,300\nkey_alpha = 1,0\n");
        var p = ParticlesIni.Parse(ini).Find("p")!;
        Assert.Equal(0.5f, p.SpeedCurve.Evaluate(50), 5);                   // implicit (0 ms, 0) start
        Assert.Equal(1f, p.SpeedCurve.Evaluate(100), 5);
        Assert.Equal(0.75f, p.SpeedCurve.Evaluate(200), 5);
        Assert.Equal(0.5f, p.SpeedCurve.Evaluate(900), 5);                  // holds the last key
        Assert.Equal(0f, p.Size.Evaluate(500));                            // no keys: 0
        Assert.Equal(0.001f, p.SinkPerMillisecond, 6);                      // weight x gravity, a speed
        Assert.Equal(255, p.AlphaAt(10));

        var s = ParticleMotion.Born(p, Vector3.Zero, Vector3.UnitX);
        Assert.True(ParticleMotion.Step(ref s, p, 16, Vector3.Zero, 0));
        Assert.Equal(0f, s.Position.X, 6);                                  // speed is 0 until the first curve update
        Assert.Equal(-0.5f * 0.002f * 16, s.Position.Y, 6);                 // constant sink per ms
        Assert.Equal(0.01f * 0.16f, s.Speed, 6);                            // speed value x key_pspeed(16 ms)
        Assert.True(ParticleMotion.Step(ref s, p, 84, Vector3.Zero, 0));
        Assert.Equal(0.01f * 0.16f * 84, s.Position.X, 5);                  // metres per millisecond x raw ms
        Assert.False(ParticleMotion.Step(ref s, p, 1000, Vector3.Zero, 0)); // past the lifetime
    }

    private static void ParticlesLightsBlade(string root, int systems)
    {
        var particles = ParticlesIni.Load(Path.Combine(root, "resource", "ini", "particles.ini"));
        Assert.Equal(systems, particles.Systems.Count);
        var splash = particles.Find("fish_splash")!;
        Assert.Equal((0.01f, 1000, 0.015f), (splash.Speed, splash.LifetimeMs, splash.WindEffect));
        Assert.Equal(-0.25f, splash.SpeedCurve.Evaluate(750), 5);
        Assert.Equal(0.38f, splash.Alpha.Evaluate(250), 5);
        Assert.True(particles.Systems.Values.Count(s => s.NonStopEmit) > 50);

        var lamp = LightsIni.Load(Path.Combine(root, "resource", "ini", "lights.ini")).Find("lamp")!;
        Assert.Equal(new Vector3(3f, 1.5f, 1f), lamp.Color);
        Assert.Equal(new Vector3(0.2f, 10f, 0.01f), lamp.Attenuation);
        Assert.Equal((0.19f, 9f, 0.5f, 1.5f), (lamp.Flicker, lamp.Frequency, lamp.FlickerSlow, lamp.FrequencySlow));
        Assert.Equal(("jmcorona.tga", 80f, 2.5f), (lamp.Corona, lamp.CoronaRange, lamp.CoronaSize));
        var flicker = new LampFlicker(lamp, seed: 3);
        float lo = 9, hi = -9;
        for (int i = 0; i < 2000; i++) { flicker.Step(16); lo = Math.Min(lo, flicker.Offset); hi = Math.Max(hi, flicker.Offset); }
        Assert.InRange(lo, -0.69f, -0.05f);                                  // |offset| <= flicker + flickerSlow
        Assert.InRange(hi, 0.05f, 0.69f);
        Assert.Equal(0f, lamp.CoronaAlpha(81f, 1f, 0f));                     // beyond the corona range
        Assert.True(lamp.CoronaAlpha(28f, 1f, 0f) > lamp.CoronaAlpha(4f, 1f, 0f));   // ramps up from 0.2 near the lamp
        Assert.True(lamp.CoronaAlpha(28f, 1f, 0f) > lamp.CoronaAlpha(70f, 1f, 0f));  // and falls off towards the range
        Assert.Equal(2.5f * 1.1f, lamp.CoronaHalfSize(1f), 5);

        var blade = BladeIni.Load(Path.Combine(root, "resource", "ini", "blade.ini"));
        Assert.Equal(33, blade.Styles.Count);
        var b10 = blade.Find(1, 0)!;
        Assert.Equal((1, 0, 10000f), (b10.Style, b10.Level, b10.LifeTime!.Value));   // "life time": a key with a space
        Assert.Equal(0x46D3D496u, b10.HeadColor);
        Assert.Equal(0x46AAE5E2u, b10.TailColor);
        Assert.Null(blade.Find(1, 1)!.LifeTime);
        Assert.Equal(b10.TailColor, b10.ColorAt(1f));
    }

    [Client121Fact] public void ParticlesLightsBlade121() => ParticlesLightsBlade(ClientInstall.Path121, 348);
    [Client070Fact] public void ParticlesLightsBlade070() => ParticlesLightsBlade(ClientInstall.Path070, 469);

    [Fact]
    public void ShaGrammar()
    {
        var sha = ShaFile.Parse("// comment\n#define REF 0x20\nblock a(int x) {\n technique t0 {\n  pass p0\n  {\n   AlphaRef = REF;\n" +
                                "   !AlphaBlendEnable = true; trailing comment\n   ColorOp[1] = Modulate2X;\n   texture[0] = \"t.tga\";\n   Render.Draw\n" +
                                "   Restore.States\n  }\n }\n}\nVertexShader vs1\n{\n decl\n {\n  stream[0];\n  float v0[3];\n }\n asm\n {\n  vs.1.0\n  mov oPos, v0 ; comment\n }\n}\n");
        Assert.Empty(sha.Warnings);
        var block = Assert.Single(sha.Blocks);
        Assert.Equal(("a", "int x"), (block.Name, block.Parameters));
        var pass = block.FirstPass!;
        Assert.Equal(6, pass.Statements.Count);
        Assert.True(pass.Statements[1].NoRestore);
        var states = pass.States;
        Assert.Equal((32, true, "modulate2x", true, true), (states.AlphaRef!.Value, states.AlphaBlendEnable!.Value, states.ColorOp(1), states.Draws, states.Restores));
        Assert.Equal("t.tga", states.Stage(0, "texture"));
        var program = Assert.Single(sha.Programs);
        Assert.Contains("float v0[3]", program.Declaration);
        Assert.Contains("mov oPos, v0", program.Assembly);
    }

    private static void ShaLibraryReads(string root)
    {
        var library = ShaLibrary.Load(root);
        Assert.Equal(58, library.Files.Count);
        Assert.Equal(199, library.Blocks.Count);
        Assert.All(library.Files, f => Assert.Empty(f.Warnings));
        var tga = library.Find("tga")!.FirstPass!.States;                 // city.sha: alpha tested and blended foliage
        Assert.Equal((true, "srcalpha", "invsrcalpha", true, "greater", 16, true), (tga.AlphaBlendEnable!.Value, tga.SrcBlend, tga.DestBlend, tga.AlphaTestEnable!.Value, tga.AlphaFunc, tga.AlphaRef!.Value, tga.ZWriteEnable!.Value));
        var blade = library.Find("blade")!.FirstPass!.States;             // additive, no z-write, no culling
        Assert.Equal(("srcalpha", "one", false, "none"), (blade.SrcBlend, blade.DestBlend, blade.ZWriteEnable!.Value, blade.CullMode));
        Assert.Equal("SeaPS_GF3Reflect", library.Find("Geforce3Sea")!.FirstPass!.States.PixelShader, ignoreCase: true);
        Assert.Contains(library.Files, f => f.Programs.Any(p => p.Name == "SeaVS_GF3Reflect" && p.Assembly.Contains("vs.1.0")));
    }

    [Client121Fact] public void ShaLibrary121() => ShaLibraryReads(ClientInstall.Path121);
    [Client070Fact] public void ShaLibrary070() => ShaLibraryReads(ClientInstall.Path070);

    [Fact]
    public void TxPaletteAndCubeOrder()
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(TxTexture.PaletteFlag); w.Write(2); w.Write(1); w.Write(1); w.Write((uint)TxFormat.P8); w.Write(2);
        var palette = new byte[TxTexture.PaletteSize];
        palette[4] = 10; palette[5] = 20; palette[6] = 30;                // entry 1
        w.Write(palette);
        w.Write(new byte[] { 1, 0 });
        var tx = TxTexture.Read(stream.ToArray());
        Assert.True(tx.HasPalette);
        Assert.Equal(new byte[] { 10, 20, 30, 255, 0, 0, 0, 255 }, tx.DecodeRgba32());
        Assert.Empty(tx.CubeFaces);
    }

    private static void StormCubeMap(string root)
    {
        var tx = TxTexture.Load(Path.Combine(root, "resource", "TEXTURES", "object", "40002092.bmp.tx"));
        Assert.True(tx.IsStormCubeLayout);
        Assert.Equal(TxTexture.StormCubeOrder, tx.CubeFaces);
        Assert.Equal(1, tx.FaceIndex(TxCubeFace.PositiveX));
        int vco = 0;
        foreach (string path in Files(root, ".tx"))
        {
            var t = TxTexture.Load(path);
            if (!t.IsCubeMap || t.IsStormCubeLayout) continue;
            vco++;
            Assert.Equal(new[] { TxCubeFace.PositiveX, TxCubeFace.NegativeX, TxCubeFace.PositiveY, TxCubeFace.NegativeY, TxCubeFace.PositiveZ, TxCubeFace.NegativeZ }, t.CubeFaces);
        }
        Assert.True(vco >= 10);
    }

    [Client121Fact] public void StormCubeMap121() => StormCubeMap(ClientInstall.Path121);
    [Client070Fact] public void StormCubeMap070() => StormCubeMap(ClientInstall.Path070);

    [Fact]
    public void IniKeysKeepInnerSpacesAndTheGlobalSection()
    {
        var ini = IniFile.Parse("modules path = DLL\n[blade]\n  life time   =  150 \nadd count=3\n[x]y]\nk=1\n[blade]\nlife time = 999\n");
        Assert.Equal("DLL", ini.Global.Get("modules path"));
        Assert.Equal("150", ini["blade"]!.Get("LIFE TIME"));               // inner space kept, case-insensitive, first match
        Assert.Null(ini["blade"]!.Get("lifetime"));
        Assert.Equal("3", ini["blade"]!.Get("add count"));
        Assert.Equal("x", ini.Sections[2].Name);                           // a section name ends at the first ']'
        Assert.Equal(2, ini.Sections.Count(s => s.Name == "blade"));       // duplicates kept in order
    }

    private static void ColRule(string root, int ignoredAtLeast)
    {
        int ignored = 0, applied = 0;
        var vertexCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string col in Files(root, ".col"))
        {
            string name = Path.GetFileNameWithoutExtension(col);
            int underscore = name.LastIndexOf('_');
            if (underscore <= 0) continue;
            string gmPath = Path.Combine(Path.GetDirectoryName(col)!, name[..underscore] + ".gm");
            if (!File.Exists(gmPath)) continue;
            if (!vertexCounts.TryGetValue(gmPath, out int vertices)) vertexCounts[gmPath] = vertices = GmModel.Load(gmPath).VertexCount;
            var colors = ColFile.Load(col);
            if (colors.Length == vertices) { applied++; continue; }
            ignored++;
            var gm = GmModel.Load(gmPath);
            uint before = gm.Buffers[0].Colors.Length > 0 ? gm.Buffers[0].Colors[0] : 0;
            Assert.False(gm.TryApplyVertexColors(colors));
            if (gm.Buffers[0].Colors.Length > 0) Assert.Equal(before, gm.Buffers[0].Colors[0]);   // the model keeps its colours
        }
        Assert.True(applied > 2000, $"{applied} applied");
        Assert.InRange(ignored, ignoredAtLeast, ignoredAtLeast + 30);
    }

    [Client121Fact] public void ColCountRule121() => ColRule(ClientInstall.Path121, 10);

    [Client070Fact]
    public void SceneCollisionTracesLand070()
    {
        var locator = new ResourceLocator(ClientInstall.Path070);
        var collision = SceneCollision.Build(locator, 1024003);                   // Athens offshore: islands and the coast
        Assert.False(collision.IsEmpty);
        // find a point of land well above the water on a coarse grid
        Vector3? land = null;
        for (int x = -1500; x <= 1500 && land == null; x += 25)
            for (int z = -1500; z <= 1500 && land == null; z += 25)
                if (collision.HeightAt(x, z) is float h && h > 8f) land = new Vector3(x, h, z);
        Assert.NotNull(land);
        var p = land!.Value;
        Assert.False(collision.LineOfSight(new Vector3(p.X - 300, 2.5f, p.Z), new Vector3(p.X + 300, 2.5f, p.Z)));   // through the island
        Assert.True(collision.LineOfSight(new Vector3(p.X - 300, 900f, p.Z), new Vector3(p.X + 300, 900f, p.Z)));    // far above it
        Assert.InRange(collision.HeightAt(p.X, p.Z)!.Value, p.Y - 0.01f, p.Y + 0.01f);
    }

    [Client070Fact]
    public void GrassExtentAndLocators070()
    {
        var root = ClientInstall.Path070;
        var types = GrassIni.Load(Path.Combine(root, "resource", "ini", "grass.ini"));
        var grass = GrassFile.Load(Path.Combine(root, "resource", "MODELS", "grass", "gr0249991.grs"));
        var type = types.Get(4);
        int cells = 0, differ = 0;
        foreach (var cell in grass.Cells)
        {
            var extent = grass.CellExtent(cell, type);
            if (extent == null) continue;
            cells++;
            Assert.True(extent.Value.MaxY > extent.Value.MinY);
            Assert.Equal(cell.MinY, extent.Value.MinY, 3);
            if (Math.Abs(cell.BoundsTop - extent.Value.MaxY) > 0.5f) differ++;
        }
        Assert.True(cells > 100 && differ > cells * 0.9, $"{differ} of {cells} cells: the +24 field is not the top");

        var locator = new ResourceLocator(root);
        var scene = SceneDefinition.Load(locator.FindScene(1024002)!);
        var points = SceneLocators.Load(locator, scene);
        Assert.NotEmpty(points.Points);
        foreach (var p in points.Points) Assert.InRange(p.YawTenths, 0, 3599);
    }
}

