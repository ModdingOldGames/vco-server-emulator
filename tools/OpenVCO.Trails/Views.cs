using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Trails;

namespace OpenVCO.Trails;

/// <summary>Pictures of a finished map for its maker: from the way in, from every place, from above, and the plan. A brown post as tall as
/// a man stands wherever somebody will stand. For this machine only: they show 0.70 pictures.</summary>
static class Views
{
    /// <summary>cameras: "x z looking-to-bearing pitch distance" divided by ";" instead of the usual ones.</summary>
    public static void Run(Maker m, ResourceLocator game, string folder, string? cameras)
    {
        Directory.CreateDirectory(folder);
        var t = m.Trail; var meshes = t.Around.Meshes(true).Concat(t.Land.Meshes(true)).Concat(t.Bodies.Where(b => m.AtFirst(b.When))).ToList();
        foreach (var p in t.Props.Where(p => m.AtFirst(p.When)))
        {
            int at = 0;
            foreach (var k in p.Thing.Load(game)) { for (int i = 0; i < k.Pos.Count; i++) { k.Pos[i] = p.Place(k.Pos[i]); k.Rgba.Add(p.LightOf(at++)); } meshes.Add(k); }
        }
        foreach (var p in m.Room.Places.Where(p => !p.IsExit))
        {
            var post = new TrailMesh { Texture = "wood.bmp", Folders = "SCENE", TwoSided = true };
            for (int i = 0; i < 4; i++) { var o = new Vector3(i is 1 or 2 ? 0.2f : -0.2f, 0, i > 1 ? 0.15f : -0.15f); foreach (float y in new[] { 0f, 1.75f }) { post.Add(new Vector3(p.X, p.Y + y, p.Z) + o, Vector3.UnitY, new(i, y)); post.Rgba.Add(TrailMesh.Pack(t.People * 0.6f)); } }
            for (int i = 0; i < 4; i++) { int a = i * 2, b = (i + 1) % 4 * 2; post.Tri(a, a + 1, b + 1); post.Tri(a, b + 1, b); }
            meshes.Add(post);
        }
        var (sky, sun) = Light.Colours(t.Hour, t.Haze); var low = Vector3.Min(sky * 1.6f + sun * 0.75f, Vector3.One);
        var views = new List<(string, Vector3, Vector3)>();
        float G(float x, float z) => m.Room.Ground!.LandAt(x, z) ?? 0;
        void See(string name, float x, float z, float bearing, float pitch, float far)
        {
            float a = bearing * MathF.PI / 180, b = pitch * MathF.PI / 180; var at = new Vector3(x, G(x, z) + 1.6f, z); var d = new Vector3(MathF.Sin(a) * MathF.Cos(b), -MathF.Sin(b), MathF.Cos(a) * MathF.Cos(b));
            views.Add((name, at - d * far, at));
        }
        if (cameras != null) { int n = 0; foreach (string c in (File.Exists(cameras) ? File.ReadAllText(cameras) : cameras).Split([';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)) { var v = c.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(float.Parse).ToArray(); See("camera" + ++n, v[0], v[1], v[2], v[3], v[4]); } }
        else
        {
            foreach (var p in m.Room.Places.Where(p => p.Name is "entrance" or "packmaster" || !p.Name.StartsWith("foe"))) See(p.Name, p.X, p.Z, p.Name == "entrance" ? p.Facing : p.Facing + 150, 14, 6);
            float s = Math.Max(t.Land.Columns, t.Land.Rows) * t.Land.Step; views.Add(("above", new(0, s * 0.85f, -s * 0.62f), new(0, 0, 0)));
        }
        foreach (var (name, eye, to) in views)
        {
            var r = new Raster(960, 540) { SkyLow = low, SkyTop = Vector3.Lerp(low, new Vector3(0.25f, 0.42f, 0.70f) * (0.3f + sun.X * 1.2f), 0.75f), Fog = low, FogFrom = t.Haze > 1 ? 10 - 9 * (t.Haze - 1) : 40 - 30 * t.Haze, FogTo = t.Haze > 1 ? 90 - 56 * (t.Haze - 1) : 260 - 170 * t.Haze }; r.Look(eye, to);
            foreach (var k in meshes.Where(k => !k.Soft)) r.Draw(k, game);
            foreach (var k in meshes.Where(k => k.Soft)) r.Draw(k, game);
            r.Save(Path.Combine(folder, name + ".png"));
        }
        // the plan, as the game draws it
        Raster.Png(Path.Combine(folder, "plan.png"), TrailPlan.Size, TrailPlan.Size, TrailPlan.Draw(t));
    }
}
